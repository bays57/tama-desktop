using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace NagiDesk
{
    // Optional real WebRTC call. Neither endpoint uses Windows audio devices.
    internal sealed class CheckCodexRtc
    {
        const int BytesPerMs=48, Frame=40*BytesPerMs;
        static bool checkPersona,checkK,checkDialogue;
        static string Phrase="たま、聞こえる？聞こえたら、おかえりって答えて。";
        readonly Stopwatch clock=new Stopwatch();
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly DispatcherFrame loop=new DispatcherFrame();
        volatile MemoryMedia media;
        bool connected,failed;
        string answer="",pending="";

        static byte[] SyntheticInput()
        {
            using(var raw=new MemoryStream())
            using(var synth=new SpeechSynthesizer()){
                string voice=null;
                foreach(var v in synth.GetInstalledVoices(CultureInfo.GetCultureInfo("ja-JP")))
                    if(v.Enabled&&v.VoiceInfo.Name.IndexOf("Haruka",StringComparison.OrdinalIgnoreCase)>=0)
                        voice=v.VoiceInfo.Name;
                if(voice==null)throw new InvalidOperationException("Haruka");
                synth.SelectVoice(voice);
                synth.SetOutputToAudioStream(raw,new SpeechAudioFormatInfo(24000,
                    AudioBitsPerSample.Sixteen,AudioChannel.Mono));
                synth.Speak(Phrase);
                byte[] source=raw.ToArray(),window=new byte[10*BytesPerMs];
                // Limit internal gaps to 100 ms and trim the SAPI lead and tail.
                using(var clipped=new MemoryStream()){
                    clipped.Write(new byte[500*BytesPerMs],0,500*BytesPerMs);
                    int end=0;
                    for(int i=0;i<source.Length;i+=window.Length){
                        int n=Math.Min(window.Length,source.Length-i);
                        Buffer.BlockCopy(source,i,window,0,n);
                        if(PcmAudio.Energy(window,n)<.025)continue;
                        int begin=Math.Max(end,i-(end==0?20:50)*BytesPerMs);
                        int next=Math.Min(source.Length,i+n+50*BytesPerMs);
                        clipped.Write(source,begin,next-begin);
                        end=next;
                    }
                    long duration=clipped.Length/BytesPerMs-500;
                    if(duration<1000||duration>9000)throw new InvalidDataException();
                    Console.WriteLine("Synthetic Haruka, 24 kHz PCM, {0} ms: {1}",duration,Phrase);
                    return clipped.ToArray();
                }
            }
        }

        sealed class KOutput : ICottonPlayer
        {
            readonly MemoryMedia device;
            readonly Action ended;
            bool closed;
            public KOutput(MemoryMedia sink,Action ended){device=sink;this.ended=ended;}
            public void Push(byte[] data){if(!closed)device.ReadLocal(data);}
            public void End(){if(!closed){closed=true;ended();}}
            public void Pause(){}
            public void Resume(){}
            public double Mouth{get{return device.Mouth;}}
            public void Dispose(){closed=true;}
        }
        sealed class MemoryMedia : ILiveMedia
        {
            readonly Action<byte[]> capture;
            readonly Stopwatch clock;
            readonly object gate=new object();
            readonly byte[] window=new byte[20*BytesPerMs];
            volatile bool active;
            long next=-1, end=-1, first=-1, last=-1;
            int sent, received, voiced, shapes, buffered;
            double current, peak;
            public MemoryMedia(Action<byte[]> capture,Stopwatch clock){this.capture=capture;this.clock=clock;}
            public void Start(){active=true;}
            public void Dispose(){active=false;}
            public double Mouth{get{lock(gate)return current;}}
            public void Feed(byte[] source,long now)
            {
                if(!active)return;
                if(next<0)next=now+40;
                if(now<next)return;
                // Pace against one monotonic clock, avoiding drift from the dispatcher.
                next=Math.Max(next+40,now+20);
                byte[] frame=new byte[Frame];
                if(sent<source.Length){
                    int n=Math.Min(Frame,source.Length-sent);
                    Buffer.BlockCopy(source,sent,frame,0,n);
                    sent+=n;
                    if(sent==source.Length){
                        lock(gate)end=now-(Frame-n)/BytesPerMs;
                        Console.WriteLine("[{0} ms] end of synthetic input",end);
                    }
                }
                capture(frame);
            }
            public void NextTurn(){
                lock(gate){
                    sent=received=voiced=shapes=buffered=0;
                    end=first=last=-1;current=peak=0;
                }
            }
            public int NativeLeaks;
            public void Play(byte[] data){if(checkK){NativeLeaks++;return;}ReadLocal(data);}
            public void ReadLocal(byte[] data)
            {
                lock(gate){
                    if(!active||end<0)return;
                    received+=data.Length;
                    // Only aggregate 20 ms windows in memory. No audio file or output device.
                    for(int i=0;i<data.Length;){
                        int n=Math.Min(data.Length-i,window.Length-buffered);
                        Buffer.BlockCopy(data,i,window,buffered,n);
                        i+=n;buffered+=n;
                        if(buffered!=window.Length)continue;
                        buffered=0;
                        current=PcmAudio.Energy(window,window.Length);
                        peak=Math.Max(peak,current);
                        if(current<.025)continue;
                        if(first<0)first=clock.ElapsedMilliseconds;
                        last=clock.ElapsedMilliseconds;
                        voiced+=20;
                        shapes|=1<<(int)(current*10);
                    }
                }
            }
            public bool Done(long now)
            {
                lock(gate)return (end>=0&&now-end>=(checkPersona?18500:12000))||
                    (first>=0&&(checkPersona?now-last>=1600:now-first>=2000));
            }
            public bool Report()
            {
                lock(gate){
                    int levels=0;
                    for(int bits=shapes;bits!=0;bits>>=1)levels+=bits&1;
                    Console.WriteLine("Received={0} ms, audible={1} ms, peak={2:F3}, mouth levels={3}, end-to-first-audio={4}",
                        received/BytesPerMs,voiced,peak,levels,first<0?"none":(first-end)+" ms");
                    if(checkK)Console.WriteLine("Direct K, native playback packets: "+NativeLeaks);
                    return voiced>=120&&peak>.05&&levels>=2&&NativeLeaks==0;
                }
            }
        }

        static string ErrorKind(string value)
        {
            string s=(value??"").ToLowerInvariant();
            if(Regex.IsMatch(s,"ログイン|認証|401|403|login|auth"))return "authentication";
            if(Regex.IsMatch(s,"制限|上限|429|limit|quota"))return "usage limit";
            if(Regex.IsMatch(s,"時間|タイムアウト|timeout|timed out"))return "timeout";
            if(Regex.IsMatch(s,"接続|通信|ice |network|connect"))return "connection";
            if(Regex.IsMatch(s,"準備|インストール|見つか|依存|音声エンジン|python"))return "runtime unavailable";
            return "unspecified (details withheld)";
        }
        void Event(string kind,string value)
        {
            if(kind=="meter"||kind=="motion")return;
            if(!ui.CheckAccess()){ui.BeginInvoke(new Action(()=>Event(kind,value)));return;}
            string label=Regex.IsMatch(kind??"",@"\A[a-z][a-z_.-]{0,30}\z")?kind:"other";
            if(checkPersona){
                if(kind=="assistant"){answer+=value;pending="";}
                if(kind=="output")pending=value;
                if(kind=="output"||kind=="input")return;
            }
            string detail="";
            if(kind=="phase"&&Regex.IsMatch(value??"",@"^[A-Za-z0-9-]{1,40}$"))detail=" "+value;
            if(kind=="user"||kind=="assistant"){
                // Allow only words from the synthetic exchange, never arbitrary model text.
                if(Regex.IsMatch(value??"",@"\A[タマたま玉多摩聞きこえるたらおかえり帰って答はいうんよさませ。！？、!?, ー〜]{1,72}\z"))
                    detail=" "+value;
            }
            if(checkK&&kind=="output")pending=value;
            if(checkK&&kind=="assistant"){answer+=value;pending="";}
            if(kind=="connected")connected=true;
            if(kind=="error"||kind=="end"){
                detail=" "+ErrorKind(value);
                failed=true;loop.Continue=false;
            }
            Console.WriteLine("[{0} ms] {1}{2}",clock.ElapsedMilliseconds,label,detail);
        }
        int Run(byte[] source)
        {
            byte[] second=null;
            if(checkDialogue){
                Phrase="今度は、一緒に遊ぼうって答えて。";
                second=SyntheticInput();
            }
            var timer=new DispatcherTimer(DispatcherPriority.Normal,ui){Interval=TimeSpan.FromMilliseconds(5)};
            timer.Tick+=delegate{
                long now=clock.ElapsedMilliseconds;
                var device=media;
                if((!connected&&now>=30000)||now>=54000){
                    Console.WriteLine(connected?"Media timeout":"Connection timeout");
                    failed=true;loop.Continue=false;return;
                }
                if(!connected||device==null)return;
                if(device.Done(now)){
                    if(second==null){loop.Continue=false;return;}
                    if(!device.Report()||!Regex.IsMatch(answer+pending,"おかえり|お帰り")){
                        failed=true;loop.Continue=false;return;
                    }
                    Console.WriteLine("First exchange completed. Starting second turn in the same session.");
                    source=second;second=null;answer=pending="";
                    device.NextTurn();
                }
                device.Feed(source,now);
            };
            using(var session=new CodexRtc(ui,Event,(capture,fail)=>media=new MemoryMedia(capture,clock),
                (started,done,error)=>new KOutput(media,done))){
                clock.Start();
                try{
                    timer.Start();
                    using(var reader=new StreamReader(typeof(Chat).Assembly.GetManifestResourceStream("NagiPersona"),Encoding.UTF8)){
                        session.Start(Chat.DirectPrompt(reader.ReadToEnd(),"日常",new System.Collections.Generic.List<string>(),""),null,checkK);
                    }
                    Dispatcher.PushFrame(loop);
                }finally{timer.Stop();}
            }
            bool success=media!=null&&media.Report()&&!failed;
            if(checkK)success=success&&second==null&&Regex.IsMatch(answer+pending,checkDialogue?"遊ぼう|あそぼう":"おかえり|お帰り");
            if(checkPersona){
                string transcript=answer+pending;
                if(!Brain.LooksLikeApiKey(transcript)&&transcript.Length<=260)
                    Console.WriteLine("Synthetic reply: "+Regex.Replace(transcript,@"[\p{C}]+"," "));
                bool name=Regex.IsMatch(transcript,"タマ|たま|玉|Tama");
                bool mark=Regex.IsMatch(transcript,"月|つき|三日づき");
                Console.WriteLine("Name={0}, crescent={1}, first person={2}",name,mark,Regex.IsMatch(transcript,"僕|ぼく|ボク"));
                success=success&&name&&mark;
            }
            return success?0:1;
        }
        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length!=1)return 2;
            checkPersona=args[0]=="--check-persona";
            checkDialogue=args[0]=="--check-dialog-k";
            checkK=checkDialogue||args[0]=="--check-direct-k";
            if(!checkPersona&&!checkK&&args[0]!="--check-webrtc")return 2;
            if(checkPersona)Phrase="君の名前と、おでこについてるもの、教えて。あと、今、どんなおやつが食べたい？";
            Console.OutputEncoding=Encoding.UTF8;
            byte[] source;
            try{source=SyntheticInput();}
            catch(Exception){Console.WriteLine("Could not synthesize Japanese Haruka in memory. No call started.");return 1;}
            try{return new CheckCodexRtc().Run(source);}
            catch(Exception ex){Console.WriteLine("Check failed: "+ErrorKind(ex.Message));return 1;}
            // Dispose requests asynchronous peer and app-server cleanup. Keep the
            // test process alive through their stop/exit timeouts after the call.
            finally{System.Threading.Thread.Sleep(4800);}
        }
    }
}
