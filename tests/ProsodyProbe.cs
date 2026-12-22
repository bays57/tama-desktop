using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Threading;
using System.Collections.Generic;

namespace NagiDesk
{
    // Opt-in local GPU probe. Replay fixed captions and record PC-generated K audio
    // into WAV files with a virtual 24 kHz sink. No account, mic or speakers.
    internal sealed class ProsodyProbe : ICottonWorker
    {
        static readonly string[] Script={
            "おかえり。",
            "このステージ、どう思う？",
            "僕だったら、宝箱をもう一つ隠すよ。",
            "ねえ、|今日は|何を|作ろっか|？",
            "うん。|その宝箱、|開けたら|逃げるの|？",
            "次の|ステージは、|どっち|がいい|？",
            "ねえ、|そこに|小さな|橋を|かけて|みない|？",
            "大丈夫|~|？",
            "風の音が|~|聞こえるね。",
            "それ、いいね！|僕も、ちょっと試してみたい。"
        };
        readonly DispatcherFrame loop=new DispatcherFrame();
        readonly DispatcherTimer tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(5)};
        readonly Stopwatch clock=new Stopwatch();
        readonly CottonWorker worker=new CottonWorker();
        readonly string folder;
        readonly List<string> parts=new List<string>();
        readonly MemoryStream audio=new MemoryStream();
        DirectSpeech speech;
        long first,dispatch,next,stamp;
        int test=-1,at;
        Action drain;
        bool ok;
        string[] incoming;

        sealed class Sink : ICottonPlayer
        {
            readonly ProsodyProbe owner;
            readonly Action finished;
            public Sink(ProsodyProbe owner,Action finished){this.owner=owner;this.finished=finished;}
            public void Push(byte[] pcm){
                if(owner.first<0)owner.first=owner.clock.ElapsedMilliseconds;
                long gap=(owner.clock.ElapsedMilliseconds-owner.first)*48-owner.audio.Length;
                if(gap>480)owner.audio.Write(new byte[gap],0,(int)gap);
                owner.audio.Write(pcm,0,pcm.Length);
            }
            public void End(){owner.drain=finished;}
            public void Pause(){}
            public void Resume(){}
            public void Dispose(){}
            public double Mouth{get{return 0;}}
        }
        ProsodyProbe(string dir){
            folder=Directory.CreateDirectory(dir).FullName;
            tick.Tick+=Tick;
        }
        public void Prepare(){}
        public void Cancel(){worker.Cancel();}
        public void Dispose(){worker.Dispose();}
        public void Speak(string text,Action<byte[]> chunk,Action done,Action<string> fail){
            if(dispatch<0)dispatch=clock.ElapsedMilliseconds;
            parts.Add(text);
            worker.Speak(text,chunk,done,fail);
        }
        void Fail(string reason){Console.WriteLine(reason);tick.Stop();loop.Continue=false;}
        void Next(){
            if(++test==Script.Length){ok=true;tick.Stop();loop.Continue=false;return;}
            incoming=Script[test].Split('|');at=0;first=dispatch=-1;stamp=60;next=0;
            parts.Clear();audio.SetLength(0);clock.Restart();
        }
        void Tick(object sender,EventArgs e){
            long now=clock.ElapsedMilliseconds;
            if(now>35000){Fail("Timeout");return;}
            while(at<incoming.Length&&now>=next){
                string piece=incoming[at++];
                if(piece=="~")next+=300;
                else{speech.Push(false,piece,now);next+=155;}
            }
            if(now>=stamp){speech.Tick(now);stamp+=120;}
            if(at==incoming.Length&&now>=next+350)speech.FinishText();
            // Real playback drains at 24 kHz. Do not start the next utterance
            // while the previous audio would still be coming out of the speaker.
            long played=now-first;
            if(drain!=null&&played>=audio.Length/48){
                Action drained=drain;drain=null;drained();
            }
            if(at<incoming.Length||speech.Active||now<next||first<0||played<audio.Length/48+300)return;
            var path=Path.Combine(folder,(test+1).ToString("00")+".wav");
            using(var writer=new BinaryWriter(File.Create(path))){
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write((int)audio.Length+36);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);
                writer.Write(24000);writer.Write(48000);writer.Write((short)2);writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write((int)audio.Length);writer.Write(audio.ToArray());
            }
            Console.WriteLine("{0:00} dispatch {1} first {2} duration {3} | {4}",test+1,dispatch,first,audio.Length/48,String.Join(" / ",parts));
            Next();
        }
        int Run(){
            var cold=Stopwatch.StartNew();
            using(speech=new DirectSpeech(this,(s,d,f)=>new Sink(this,d),Fail)){
                worker.PrepareDirect(delegate{
                    Console.WriteLine("Ready in "+cold.ElapsedMilliseconds+" ms");
                    Next();tick.Start();
                },Fail);
                Dispatcher.PushFrame(loop);
            }
            return ok?0:1;
        }
        [STAThread]static int Main(string[] args){
            if(args.Length!=1||!CottonSettings.Available)return 2;
            Console.OutputEncoding=Encoding.UTF8;
            return new ProsodyProbe(args[0]).Run();
        }
    }
}
