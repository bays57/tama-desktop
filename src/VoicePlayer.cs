using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text;
using System.Windows.Threading;

namespace NagiDesk
{
    // UI-thread preview of an already processed, finite PCM clip. SoundPlayer
    // has no position callback, so animate against the clip's sample clock.
    internal sealed class VoicePlayer : IDisposable
    {
        const int Rate=24000, BytesPerMs=Rate*2/1000;
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly Stopwatch clock=new Stopwatch();
        readonly DispatcherTimer timer;
        readonly byte[] window=new byte[20*BytesPerMs];
        readonly Action<double> level;
        readonly Action ended;
        readonly Func<MemoryStream,Action> start;
        MemoryStream wave;
        Action stop;
        bool disposed;

        public VoicePlayer(Action<double> level,Action ended):this(level,ended,StartSound){}
        internal VoicePlayer(Action<double> level,Action ended,Func<MemoryStream,Action> start)
        {
            if(level==null||ended==null||start==null)throw new ArgumentNullException();
            this.level=level;this.ended=ended;this.start=start;
            timer=new DispatcherTimer(DispatcherPriority.Render,ui){Interval=TimeSpan.FromMilliseconds(20)};
            timer.Tick+=Tick;
        }
        static Action StartSound(MemoryStream stream)
        {
            var player=new SoundPlayer(stream);
            try{
                player.Load();
                player.Play();
            }catch(Exception ex){
                player.Dispose();
                throw new InvalidOperationException("試聴できません。音声の出力先を確認してください。",ex);
            }
            return delegate{try{player.Stop();}finally{player.Dispose();}};
        }
        static MemoryStream Pack(byte[] pcm)
        {
            if(pcm==null)throw new ArgumentNullException("pcm");
            if(pcm.Length==0||(pcm.Length&1)!=0)throw new ArgumentException("試聴音声の形式が正しくありません。","pcm");
            var stream=new MemoryStream(checked(44+pcm.Length));
            using(var writer=new BinaryWriter(stream,Encoding.ASCII,true)){
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36+pcm.Length);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1); // PCM
                writer.Write((short)1); // mono
                writer.Write(Rate);
                writer.Write(Rate*2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(pcm.Length);
                writer.Write(pcm);
            }
            stream.Position=0;
            return stream;
        }
        // Match the level of finite auditions. A single gain per take preserves dynamics.
        // Leave the encrypted source and the live call stream untouched.
        internal static byte[] ForComparison(byte[] pcm)
        {
            if(pcm==null||pcm.Length<2||(pcm.Length&1)!=0)throw new InvalidDataException();
            var samples=new short[pcm.Length/2];
            Buffer.BlockCopy(pcm,0,samples,0,pcm.Length);
            double peak=0,power=0;
            foreach(double s in samples){peak=Math.Max(peak,Math.Abs(s));power+=s*s;}
            if(peak<1)throw new InvalidDataException();
            // Aim for -23 dBFS RMS, with a -3 dBFS peak ceiling and at most 6 dB boost.
            double gain=Math.Min(2,Math.Min(23196/peak,2320/Math.Sqrt(power/samples.Length)));
            for(int i=0;i<samples.Length;i++)samples[i]=(short)Math.Round(samples[i]*gain);
            var scaled=new byte[pcm.Length];
            Buffer.BlockCopy(samples,0,scaled,0,scaled.Length);
            return scaled;
        }
        public void Play(byte[] pcm)
        {
            ui.VerifyAccess();
            if(disposed)throw new ObjectDisposedException("VoicePlayer");
            Stop();
            if(disposed||wave!=null)return; // A level callback can start a replacement.
            var stream=Pack(pcm);
            try{stop=start(stream);}
            catch{stream.Dispose();throw;}
            wave=stream;
            clock.Restart();
            timer.Start();
            Advance(0);
        }
        void Tick(object sender,EventArgs args){Advance(clock.ElapsedMilliseconds);}
        internal void Advance(long elapsedMs)
        {
            ui.VerifyAccess();
            if(wave==null)return;
            if(elapsedMs>=(wave.Length-44+BytesPerMs-1)/BytesPerMs){
                Stop();
                if(!disposed&&wave==null)ended();
                return;
            }
            long offset=44+Math.Max(0,elapsedMs)*BytesPerMs;
            int count=(int)Math.Min(window.Length,wave.Length-offset);
            Buffer.BlockCopy(wave.GetBuffer(),(int)offset,window,0,count);
            level(PcmAudio.Energy(window,count));
        }
        public void Stop()
        {
            ui.VerifyAccess();
            if(wave==null)return;
            timer.Stop();
            clock.Reset();
            var stream=wave;
            var release=stop;
            wave=null;stop=null;
            try{release();}
            finally{stream.Dispose();level(0);}
        }
        public void Dispose()
        {
            ui.VerifyAccess();
            if(disposed)return;
            disposed=true;
            timer.Tick-=Tick;
            Stop();
        }
    }
}
