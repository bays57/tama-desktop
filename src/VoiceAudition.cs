using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace NagiDesk
{
    // One isolated exchange. No personal context, OS capture device or speaker.
    internal sealed class VoiceAudition : ILiveMedia
    {
        const int Rate=48; // bytes per ms, mono s16le
        readonly MemoryStream reply=new MemoryStream();
        readonly Stopwatch elapsed=new Stopwatch();
        readonly object gate=new object();
        readonly TaskCompletionSource<bool> done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<byte[]> input;
        byte[] cue;
        int sent,first=-1,last,voiced;
        long next=40,spoken;
        string caption="",partial="";
        bool active;
        public double Mouth{get{return 0;}}
        public void Start(){active=true;elapsed.Start();}
        public void Dispose(){lock(gate)active=false;}
        public void Play(byte[] data){
            lock(gate){
                if(!active||reply.Length>=20000*Rate)return;
                if(PcmAudio.Energy(data,data.Length)>.024){
                    if(first<0)first=(int)reply.Length;
                    last=(int)reply.Length+data.Length;
                    voiced+=data.Length;
                    spoken=elapsed.ElapsedMilliseconds;
                }
                reply.Write(data,0,data.Length);
            }
        }
        static byte[] Cue(){
            using(var bytes=new MemoryStream())
            using(var voice=new SpeechSynthesizer()){
                string name=null;
                foreach(var v in voice.GetInstalledVoices(CultureInfo.GetCultureInfo("ja-JP"))){
                    if(!v.Enabled)continue;
                    name=v.VoiceInfo.Name;
                    if(name.Contains("Haruka"))break;
                }
                if(name==null)throw new InvalidOperationException("Windows の日本語音声が必要です。");
                voice.SelectVoice(name);
                voice.SetOutputToAudioStream(bytes,new SpeechAudioFormatInfo(24000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
                voice.Rate=2;
                voice.Speak("次のセリフだけ、そのまま言って。"+VoiceStyle.Sample);
                return CompactCue(bytes.ToArray());
            }
        }
        // Limit internal SAPI pauses so the other side will wait for the full cue.
        internal static byte[] CompactCue(byte[] source){
            using(var result=new MemoryStream()){
                var window=new byte[Rate*10];
                result.Write(new byte[450*Rate],0,450*Rate);
                int end=0;
                for(int i=0;i<source.Length;i+=window.Length){
                    int n=Math.Min(window.Length,source.Length-i);
                    Buffer.BlockCopy(source,i,window,0,n);
                    if(PcmAudio.Energy(window,n)<.015)continue;
                    int begin=Math.Max(end,i-65*Rate);
                    end=Math.Min(source.Length,i+n+65*Rate);
                    result.Write(source,begin,end-begin);
                }
                if(end==0)throw new InvalidDataException();
                return result.ToArray();
            }
        }
        internal static bool Matches(string s){
            string text=Regex.Replace(s??"", @"[\s\p{P}ー〜～]+","").Replace("ねぇ","ねえ")
                .Replace("お帰り","おかえり").Replace("きょう","今日").Replace("あそび","遊び").Replace("おもいついた","思いついた");
            return text=="おかえりねえ今日はどんな遊びを思いついたの";
        }
        void Event(string kind,string text){
            if(kind=="output")partial=text;
            if(kind=="assistant"){caption+=text;partial="";}
            if(kind=="end"||kind=="error")done.TrySetException(new InvalidOperationException(text));
        }
        void Tick(){
            if(!active)return;
            long now=elapsed.ElapsedMilliseconds;
            if(now>=next){
                next=Math.Max(next+40,now+20);
                var frame=new byte[40*Rate];
                int n=Math.Min(frame.Length,cue.Length-sent);
                if(n>0){Buffer.BlockCopy(cue,sent,frame,0,n);sent+=n;}
                input(frame);
            }
            lock(gate){
                if(first>=0&&now-spoken>=1150&&voiced>=800*Rate&&Matches(caption+partial))done.TrySetResult(true);
                else if(now>=17500||first>=0&&now-spoken>=3000)
                    done.TrySetException(new InvalidOperationException(first<0?"試聴の音声が届きませんでした。":"試聴の台詞が一致しませんでした。もう一度お試しください。"));
            }
        }
        byte[] Clip(){
            lock(gate){
                int begin=Math.Max(0,first-130*Rate),end=Math.Min((int)reply.Length,last+240*Rate);
                if(first<0||end-begin<1200*Rate||end-begin>10000*Rate)throw new InvalidDataException();
                var pcm=new byte[end-begin];
                Buffer.BlockCopy(reply.GetBuffer(),begin,pcm,0,pcm.Length);
                return pcm;
            }
        }
        internal static async Task<byte[]> GenerateAsync(VoiceStyle style,CancellationToken token){
            var ui=Dispatcher.CurrentDispatcher;
            token.ThrowIfCancellationRequested();
            var device=new VoiceAudition{cue=await Task.Run(()=>Cue(),token)};
            ui.VerifyAccess();
            token.ThrowIfCancellationRequested();
            var timer=new DispatcherTimer(DispatcherPriority.Normal,ui){Interval=TimeSpan.FromMilliseconds(6)};
            timer.Tick+=delegate{device.Tick();};
            using(var rtc=new CodexRtc(ui,device.Event,(feed,fail)=>{device.input=feed;return device;}))
            using(token.Register(()=>device.done.TrySetCanceled())){
                try{
                    rtc.Start(DirectSession.Audition(style.Script()),style);
                    timer.Start();
                    await device.done.Task;
                    token.ThrowIfCancellationRequested();
                    return device.Clip();
                }finally{timer.Stop();}
            }
        }
    }
}
