using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace NagiDesk
{
    // One utterance, mono signed PCM16LE at 24 kHz. Everything including
    // cancellation and callbacks is serialized by the owning WPF dispatcher.
    internal sealed class CottonPlayer : ICottonPlayer
    {
        internal interface IOutput : IDisposable
        {
            void Pause();
            void Resume();
            void Write(int slot,byte[] bytes,int length);
            bool Done(int slot);
            long Position(long completed,long submitted);
        }
        const int Block=960, Slots=8, Limit=60*48000;
        const string OutputError="音声を再生できません。Windows の出力先を確認してください。";
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer timer;
        readonly Stopwatch progress=new Stopwatch();
        readonly Action started,finished;
        readonly Action<string> error;
        readonly Func<IOutput> open;
        readonly byte[] scratch=new byte[Block];
        readonly long[] endAt=new long[Slots];
        readonly double[] energy=new double[Slots];
        byte[] queue=new byte[8192];
        int offset,count,head,busy;
        long completed,submitted;
        bool announced,running,paused,ended,closed;
        IOutput device;

        public CottonPlayer(Action started,Action finished,Action<string> error)
            :this(started,finished,error,()=>new WaveOut()){}

        internal CottonPlayer(Action started,Action finished,Action<string> error,Func<IOutput> open)
        {
            if(started==null||finished==null||error==null||open==null)throw new ArgumentNullException();
            this.started=started;this.finished=finished;this.error=error;this.open=open;
            timer=new DispatcherTimer(DispatcherPriority.Normal,ui);
            timer.Interval=TimeSpan.FromMilliseconds(16);
            timer.Tick+=Tick;
        }
        public double Mouth
        {
            get{
                ui.VerifyAccess();
                if(closed)return -1;
                if(paused)return 0;
                if(!announced)return -1;
                if(busy==0)return 0;
                long at=device.Position(completed,submitted);
                for(int i=0;i<busy;i++){
                    int slot=(head+i)%Slots;
                    if(at<endAt[slot])return energy[slot];
                }
                return 0;
            }
        }
        public void Push(byte[] chunk)
        {
            ui.VerifyAccess();
            if(closed||ended||chunk==null||chunk.Length==0)return;
            if(chunk.Length>Limit-count){Fail("音声の再生待ちが長すぎます。");return;}
            // Copy at the boundary: the producer may immediately reuse its
            // packet. Also carry split samples across arbitrary pipe reads.
            if(offset+count+chunk.Length>queue.Length){
                int need=count+chunk.Length;
                byte[] next=need<=queue.Length?queue:new byte[Math.Min(Limit,Math.Max(need,queue.Length*2))];
                Buffer.BlockCopy(queue,offset,next,0,count);
                queue=next;offset=0;
            }
            Buffer.BlockCopy(chunk,0,queue,offset+count,chunk.Length);
            count+=chunk.Length;
            Poll();
        }
        public void End()
        {
            ui.VerifyAccess();
            if(closed||ended)return;
            ended=true;
            if((count&1)!=0){Fail("音声データが途中で途切れました。");return;}
            Poll();
        }
        public void Pause()
        {
            ui.VerifyAccess();
            if(closed||paused)return;
            paused=true;
            if(running){
                try{device.Pause();}
                catch(Exception){Fail(OutputError);return;}
                running=false;
            }
            Poll();
        }
        public void Resume()
        {
            ui.VerifyAccess();
            if(closed||!paused)return;
            paused=false;
            Poll();
        }
        void Tick(object sender,EventArgs args){Poll();}

        internal void Poll()
        {
            ui.VerifyAccess();
            if(closed)return;
            try{
                while(busy>0&&device.Done(head)){
                    completed=endAt[head];head=(head+1)%Slots;busy--;
                    progress.Restart();
                }
                if(busy>0&&running&&progress.ElapsedMilliseconds>5000){
                    throw new InvalidOperationException();
                }
                if(!paused&&count>=2){
                    if(device==null){device=open();device.Pause();}
                    if(busy==0)progress.Restart();
                    while(busy<Slots&&count>=2&&(count>=Block||ended||busy==0)){
                        int slot=(head+busy)%Slots;
                        int length=Math.Min(count,Block)&~1;
                        Buffer.BlockCopy(queue,offset,scratch,0,length);
                        device.Write(slot,scratch,length);
                        energy[slot]=PcmAudio.Energy(scratch,length);
                        submitted+=length;endAt[slot]=submitted;busy++;
                        offset+=length;count-=length;
                    }
                    if(count==0)offset=0;
                }
            }catch(Exception){Fail(OutputError);return;}

            // WHDR_DONE on *every* buffer is the drain signal. The reported
            // playback clock can lead the actual output, so only use it for lips.
            if(ended&&count==0&&busy==0){Dispose();finished();return;}
            if(busy>0&&!announced){
                announced=true;
                started(); // gate speaker-mode recognition before the first sample
                if(closed)return;
            }
            if(!paused&&busy>0&&!running){
                try{device.Resume();}
                catch(Exception){Fail(OutputError);return;}
                running=true;progress.Restart();
            }
            if(busy>0&&(!paused||(ended&&count==0))){
                var interval=TimeSpan.FromMilliseconds(paused?120:16);
                if(timer.Interval!=interval)timer.Interval=interval;
                if(!timer.IsEnabled)timer.Start();
            }else timer.Stop();
        }
        void Fail(string reason){Dispose();error(reason);}
        public void Dispose()
        {
            ui.VerifyAccess();
            if(closed)return;
            closed=true;timer.Stop();timer.Tick-=Tick;
            queue=null;busy=count=0;
            if(device!=null){device.Dispose();device=null;}
        }

        // A small reusable ring of unmanaged blocks. CALLBACK_NULL keeps
        // managed callbacks out of the driver and teardown free of races.
        sealed class WaveOut : IOutput
        {
            [StructLayout(LayoutKind.Sequential,Pack=2)]
            struct Format{internal ushort Tag,Channels;internal int Rate,BytesPerSecond;internal ushort Align,Bits,Extra;}
            [StructLayout(LayoutKind.Sequential)]
            struct Header
            {
                internal IntPtr Data;
                internal int Length,Recorded;
                internal IntPtr User;
                internal uint Flags,Loops;
                internal IntPtr Next,Reserved;
            }
            [StructLayout(LayoutKind.Sequential)]
            struct Clock{internal uint Unit,Value,Extra;}
            static readonly int Size=Marshal.SizeOf(typeof(Header));
            static readonly int Flags=Marshal.OffsetOf(typeof(Header),"Flags").ToInt32();
            readonly IntPtr[] buffers=new IntPtr[Slots];
            int prepared;
            IntPtr handle;
            internal WaveOut()
            {
                var format=new Format{Tag=1,Channels=1,Rate=24000,BytesPerSecond=48000,Align=2,Bits=16};
                Check(waveOutOpen(out handle,0xffffffff,ref format,IntPtr.Zero,IntPtr.Zero,0));
                try{
                    for(int i=0;i<Slots;i++){
                        IntPtr h=buffers[i]=Marshal.AllocHGlobal(Size+Block);
                        Marshal.StructureToPtr(new Header{Data=IntPtr.Add(h,Size),Length=Block},h,false);
                        Check(waveOutPrepareHeader(handle,h,Size));prepared++;
                    }
                }catch{Dispose();throw;}
            }
            static void Check(uint code){if(code!=0)throw new InvalidOperationException();}
            public void Pause(){Check(waveOutPause(handle));}
            public void Resume(){Check(waveOutRestart(handle));}
            public bool Done(int slot){return (Marshal.ReadInt32(buffers[slot],Flags)&1)!=0;}
            public void Write(int slot,byte[] bytes,int length)
            {
                IntPtr h=buffers[slot];
                Marshal.Copy(bytes,0,IntPtr.Add(h,Size),length);
                Marshal.WriteInt32(h,IntPtr.Size,length);
                Check(waveOutWrite(handle,h,Size));
            }
            public long Position(long completed,long submitted)
            {
                var clock=new Clock{Unit=4};
                if(waveOutGetPosition(handle,ref clock,12)!=0)return completed;
                return PcmAudio.ClockBytes(clock.Unit,clock.Value,completed,submitted);
            }
            public void Dispose()
            {
                if(handle==IntPtr.Zero)return;
                for(int i=0;i<prepared;i++){
                    if((Marshal.ReadInt32(buffers[i],Flags)&16)!=0){waveOutReset(handle);break;} // WHDR_INQUEUE
                }
                for(int i=0;i<buffers.Length;i++){
                    if(buffers[i]==IntPtr.Zero)continue;
                    if(i<prepared&&waveOutUnprepareHeader(handle,buffers[i],Size)!=0)continue;
                    Marshal.FreeHGlobal(buffers[i]);buffers[i]=IntPtr.Zero;
                }
                // Failed unprepare can leave the driver owning memory. Free
                // those blocks only after the device has actually closed.
                if(waveOutClose(handle)==0)
                    foreach(var ptr in buffers)if(ptr!=IntPtr.Zero)Marshal.FreeHGlobal(ptr);
                handle=IntPtr.Zero;
            }
            const string Lib="winmm.dll";
            [DllImport(Lib)]static extern uint waveOutOpen(out IntPtr h,uint dev,ref Format f,IntPtr signal,IntPtr instance,uint flags);
            [DllImport(Lib)]static extern uint waveOutPrepareHeader(IntPtr h,IntPtr p,int n);
            [DllImport(Lib)]static extern uint waveOutWrite(IntPtr h,IntPtr p,int n);
            [DllImport(Lib)]static extern uint waveOutPause(IntPtr h);
            [DllImport(Lib)]static extern uint waveOutRestart(IntPtr h);
            [DllImport(Lib)]static extern uint waveOutGetPosition(IntPtr h,ref Clock c,int size);
            [DllImport(Lib)]static extern uint waveOutReset(IntPtr h);
            [DllImport(Lib)]static extern uint waveOutUnprepareHeader(IntPtr h,IntPtr p,int n);
            [DllImport(Lib)]static extern uint waveOutClose(IntPtr h);
        }
    }
}
